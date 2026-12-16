using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;

namespace ByteDozor.Windows;

internal partial class WatchWindow
{
    private async void Speed_Click(object sender,RoutedEventArgs e)
    {
        if(!Confirm("Скачать тестовые данные с speedtest.selectel.ru? Будет израсходовано около 10 МБ. Сервер увидит ваш внешний адрес.")) return;
        DownloadTest.IsEnabled=false;
        ResultText.Text="Измеряем скорость загрузки…";
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false});
            using var response=await client.GetAsync("https://speedtest.selectel.ru/10MB",HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            response.EnsureSuccessStatusCode();
            if(response.Content.Headers.ContentLength is >11000000) throw new InvalidDataException();
            using var data=await response.Content.ReadAsStreamAsync(timeout.Token);
            long count=0;
            byte[] block=new byte[65536];
            var timer=Stopwatch.StartNew();
            int len;
            while((len=await data.ReadAsync(block,timeout.Token))>0)
            {
                count+=len;
                if(count>11000000)throw new InvalidDataException();
            }
            if(count<9900000)throw new InvalidDataException();
            double speed=count*8/1e6/Math.Max(.001,timer.Elapsed.TotalSeconds);
            speedNote=$"{DateTime.Now:HH:mm}   ·   Загрузка с Selectel {speed:N1} Мбит/с   ·   {BytesConverter.Format(count)}";
            ResultText.Text=speedNote+". Результат для одного соединения.";
        }
        catch(Exception){ResultText.Text="Замер не завершён. Проверьте подключение.";}
        finally {DownloadTest.IsEnabled=true;}
    }
    private string speedNote="";
    private void Selectel_Click(object sender,RoutedEventArgs e)
    {
        try{Process.Start(new ProcessStartInfo("https://selectel.ru/speedtest/"){UseShellExecute=true});}
        catch(Exception){ResultText.Text="Откройте selectel.ru/speedtest в браузере.";}
    }
    [DllImport("iphlpapi.dll")]
    private static extern int GetIpNetTable(IntPtr table,ref int size,bool sort);
    internal static IPAddress[] RecentNeighbors()
    {
        int size=0;
        if(GetIpNetTable(IntPtr.Zero,ref size,false)!=122 || size<4 || size>4_000_000)return [];
        var table=Marshal.AllocHGlobal(size);
        try
        {
            if(GetIpNetTable(table,ref size,false)!=0)return [];
            // MIB_IPNETROW: index, address length, 8-byte physical address, IPv4, type.
            int count=Math.Min(Marshal.ReadInt32(table),(size-4)/24);
            var result=new HashSet<IPAddress>();
            for(int i=0;i<count;i++)
            {
                int offset=4+i*24;
                if(Marshal.ReadInt32(table,offset+20)!=3)continue;
                var ip=new IPAddress(unchecked((uint)Marshal.ReadInt32(table,offset+16)));
                var b=ip.GetAddressBytes();
                if(b[0]==10 || b[0]==192 && b[1]==168 || b[0]==172 && b[1] is >=16 and <=31) result.Add(ip);
            }
            return result.ToArray();
        }
        finally{Marshal.FreeHGlobal(table);}
    }
    private void Neighbors_Click(object sender,RoutedEventArgs e)
    {
        if(prefs.PrivateScreen)return;
        try
        {
            var ips=RecentNeighbors();
            ResultText.Text=ips.Length==0?"Нет записей о соседних устройствах в кэше Windows.":
                "Недавние локальные адреса в кэше Windows    ·    "+string.Join("   ·   ",ips.Take(24).Select(x=>x.ToString()))+
                ". Включая шлюз. Не все устройства могут быть сейчас в сети.";
        }
        catch(Exception){ResultText.Text="Кэш сети недоступен.";}
    }
}
